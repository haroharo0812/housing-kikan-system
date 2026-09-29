namespace HousingErp.Core.Models;

/*====================================================================
 * ① 戸建住宅販売事業
 *==================================================================*/

public sealed class Subdivision
{
    public int SubdivisionId { get; set; }
    public string SubdivisionCode { get; set; } = "";
    public string SubdivisionName { get; set; } = "";
    public string? Prefecture { get; set; }
    public string? Address { get; set; }
    public int TotalLots { get; set; }
    public DateTime? SalesStartDate { get; set; }
    public string Status { get; set; } = "PLAN";
    public int? DepartmentId { get; set; }
    public string? Remarks { get; set; }

    /* 一覧用の集計 */
    public int LotCount { get; set; }
    public int SoldCount { get; set; }
    public decimal TotalListPrice { get; set; }

    public string StatusName => Codes.SubdivisionStatusName(Status);
    public override string ToString() => SubdivisionName;
}

public sealed class LandAcquisition
{
    public int LandId { get; set; }
    public string LandNo { get; set; } = "";
    public int? SubdivisionId { get; set; }
    public string SubdivisionName { get; set; } = "";
    public string LandName { get; set; } = "";
    public string? Address { get; set; }
    public decimal LandArea { get; set; }
    public int? SellerPartnerId { get; set; }
    public string SellerName { get; set; } = "";
    public DateTime? ContractDate { get; set; }
    public DateTime? SettlementDate { get; set; }
    public decimal LandPrice { get; set; }
    public decimal BrokerFee { get; set; }
    public decimal OtherCost { get; set; }
    public decimal TotalCost { get; set; }
    public string Status { get; set; } = "PLAN";
    public string? Remarks { get; set; }

    /// <summary>坪単価 (1 坪 = 3.305785 m2)。</summary>
    public decimal PricePerTsubo =>
        LandArea <= 0 ? 0 : Math.Round(TotalCost / (LandArea / 3.305785m), 0);

    public string StatusName => Codes.LandStatusName(Status);
}

public sealed class HouseLot
{
    public int LotId { get; set; }
    public string LotNo { get; set; } = "";
    public int? SubdivisionId { get; set; }
    public string SubdivisionName { get; set; } = "";
    public int? LandId { get; set; }
    public string LotName { get; set; } = "";
    public string SaleType { get; set; } = "BUILT";
    public string? Address { get; set; }
    public decimal LandArea { get; set; }
    public decimal BuildingArea { get; set; }
    public string? FloorPlan { get; set; }
    public int? PlanItemId { get; set; }
    public string PlanName { get; set; } = "";
    public decimal ListPrice { get; set; }
    public decimal LandCost { get; set; }
    public decimal BuildingBudget { get; set; }
    public string Status { get; set; } = "PLAN";
    public int? SalesUserId { get; set; }
    public string SalesUserName { get; set; } = "";
    public DateTime? CompletionDate { get; set; }
    public string? Remarks { get; set; }

    public string StatusName => Codes.LotStatusName(Status);
    public string SaleTypeName => Codes.SaleTypeName(SaleType);
    public override string ToString() => $"{LotNo} {LotName}";
}

/// <summary>区画別採算 (v_lot_profit)。</summary>
public sealed class LotProfit
{
    public int LotId { get; set; }
    public string LotNo { get; set; } = "";
    public string LotName { get; set; } = "";
    public string Status { get; set; } = "";
    public string SubdivisionName { get; set; } = "";
    public decimal ListPrice { get; set; }
    public int? ContractId { get; set; }
    public string ContractNo { get; set; } = "";
    public decimal ContractAmount { get; set; }
    public decimal LandCost { get; set; }
    public decimal ActualCost { get; set; }
    public decimal TotalCost { get; set; }
    public decimal GrossProfit { get; set; }

    public decimal ProfitRate =>
        ContractAmount <= 0 ? 0 : Math.Round(GrossProfit / ContractAmount * 100, 1);
    public string StatusName => Codes.LotStatusName(Status);
}

public sealed class Lead
{
    public int LeadId { get; set; }
    public string LeadNo { get; set; } = "";
    public string LeadName { get; set; } = "";
    public string? LeadKana { get; set; }
    public string? Tel { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string SourceType { get; set; } = "WEB";
    public DateTime InquiryDate { get; set; } = DateTime.Today;
    public string? DesiredArea { get; set; }
    public decimal BudgetAmount { get; set; }
    public int FamilySize { get; set; }
    public string Rank { get; set; } = "C";
    public string Status { get; set; } = "OPEN";
    public int? SalesUserId { get; set; }
    public string SalesUserName { get; set; } = "";
    public int? PartnerId { get; set; }
    public string? LostReason { get; set; }
    public string? Remarks { get; set; }

    public int VisitCount { get; set; }
    public DateTime? LastVisitDate { get; set; }

    public string StatusName => Codes.LeadStatusName(Status);
    public string SourceTypeName => Codes.LeadSourceName(SourceType);
    public override string ToString() => $"{LeadNo} {LeadName}";
}

public sealed class VisitLog
{
    public int VisitId { get; set; }
    public int LeadId { get; set; }
    public string LeadName { get; set; } = "";
    public DateTime VisitDate { get; set; } = DateTime.Today;
    public string VisitType { get; set; } = "SHOWROOM";
    public int? LotId { get; set; }
    public string LotName { get; set; } = "";
    public int? StaffUserId { get; set; }
    public string StaffUserName { get; set; } = "";
    public string Content { get; set; } = "";
    public string? NextAction { get; set; }
    public DateTime? NextActionDate { get; set; }

    public string VisitTypeName => Codes.VisitTypeName(VisitType);
}

public sealed class SalesContract
{
    public int ContractId { get; set; }
    public string ContractNo { get; set; } = "";
    public DateTime ContractDate { get; set; } = DateTime.Today;
    public int LotId { get; set; }
    public string LotNo { get; set; } = "";
    public string LotName { get; set; } = "";
    public int? LeadId { get; set; }
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string ContractType { get; set; } = "SALE";
    public decimal LandPrice { get; set; }
    public decimal BuildingPrice { get; set; }
    public decimal OptionPrice { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal LoanAmount { get; set; }
    public int? LoanBankId { get; set; }
    public string LoanBankName { get; set; } = "";
    public bool LoanApproved { get; set; }
    public DateTime? PlannedHandover { get; set; }
    public int? SalesUserId { get; set; }
    public string SalesUserName { get; set; } = "";
    public string Status { get; set; } = "DRAFT";
    public string? CancelReason { get; set; }
    public string? Remarks { get; set; }
    public List<ContractSchedule> Schedules { get; set; } = new();

    /// <summary>自己資金 = 総額 - 借入額。</summary>
    public decimal OwnFunds => TotalAmount - LoanAmount;
    public string StatusName => Codes.ContractStatusName(Status);
    public string ContractTypeName => Codes.ContractTypeName(ContractType);
    public override string ToString() => $"{ContractNo} {PartnerName}";
}

public sealed class ContractSchedule
{
    public int ScheduleId { get; set; }
    public int ContractId { get; set; }
    public int SeqNo { get; set; }
    public string PaymentType { get; set; } = "DEPOSIT";
    public DateTime PlannedDate { get; set; } = DateTime.Today;
    public decimal PlannedAmount { get; set; }
    public int? InvoiceId { get; set; }
    public decimal ReceivedAmount { get; set; }
    public DateTime? ReceivedDate { get; set; }
    public string Status { get; set; } = "PLAN";
    public string? Note { get; set; }

    public string PaymentTypeName => Codes.ScheduleTypeName(PaymentType);
    public string StatusName => Codes.ScheduleStatusName(Status);
}

public sealed class Construction
{
    public int ConstructionId { get; set; }
    public string ConstructionNo { get; set; } = "";
    public string SegmentCode { get; set; } = "01";
    public int? LotId { get; set; }
    public string LotName { get; set; } = "";
    public int? DevProjectId { get; set; }
    public string ConstructionName { get; set; } = "";
    public int? ContractorId { get; set; }
    public string ContractorName { get; set; } = "";
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? ActualStart { get; set; }
    public DateTime? ActualEnd { get; set; }
    public decimal BudgetAmount { get; set; }
    public decimal ActualCost { get; set; }
    public decimal ProgressRate { get; set; }
    public string Status { get; set; } = "PLAN";
    public int? SiteManagerId { get; set; }
    public string SiteManagerName { get; set; } = "";
    public string? Remarks { get; set; }
    public List<ConstructionProgress> Steps { get; set; } = new();

    /// <summary>予算に対する消化差額。マイナスなら予算超過。</summary>
    public decimal CostVariance => BudgetAmount - ActualCost;
    public bool IsOverBudget => ActualCost > BudgetAmount;
    public string StatusName => Codes.ConstructionStatusName(Status);
    public override string ToString() => $"{ConstructionNo} {ConstructionName}";
}

public sealed class ConstructionProgress
{
    public int ProgressId { get; set; }
    public int ConstructionId { get; set; }
    public int StepNo { get; set; }
    public string StepName { get; set; } = "";
    public DateTime? PlannedDate { get; set; }
    public DateTime? ActualDate { get; set; }
    public decimal ProgressRate { get; set; }
    public int? CheckedBy { get; set; }
    public string CheckedByName { get; set; } = "";
    public string? Note { get; set; }

    public bool IsDone => ActualDate.HasValue;
    /// <summary>予定日を過ぎているのに実績が入っていない工程。</summary>
    public bool IsDelayed => !IsDone && PlannedDate.HasValue && PlannedDate.Value < DateTime.Today;
}

public sealed class Budget
{
    public int BudgetId { get; set; }
    public string BudgetNo { get; set; } = "";
    public string SegmentCode { get; set; } = "01";
    public int? ConstructionId { get; set; }
    public string ConstructionName { get; set; } = "";
    public int? DevProjectId { get; set; }
    public string BudgetName { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public int Version { get; set; } = 1;
    public string Status { get; set; } = "DRAFT";
    public List<BudgetLine> Lines { get; set; } = new();

    public string StatusName => Codes.BudgetStatusName(Status);
}

public sealed class BudgetLine
{
    public int LineId { get; set; }
    public int BudgetId { get; set; }
    public int LineNumber { get; set; }
    public string CostType { get; set; } = "OUTSOURCE";
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string? UnitName { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int? SupplierId { get; set; }
    public string SupplierName { get; set; } = "";

    public string CostTypeName => Codes.CostTypeName(CostType);
}

public sealed class PurchaseOrder
{
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = "";
    public DateTime OrderDate { get; set; } = DateTime.Today;
    public string SegmentCode { get; set; } = "01";
    public int? ConstructionId { get; set; }
    public string ConstructionName { get; set; } = "";
    public int? DevProjectId { get; set; }
    public int? RepairOrderId { get; set; }
    public int SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public string Subject { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime? DeliveryDate { get; set; }
    public string Status { get; set; } = "DRAFT";
    public List<PurchaseOrderLine> Lines { get; set; } = new();

    public string StatusName => Codes.PurchaseStatusName(Status);
}

public sealed class PurchaseOrderLine
{
    public int LineId { get; set; }
    public int OrderId { get; set; }
    public int LineNumber { get; set; }
    public string CostType { get; set; } = "OUTSOURCE";
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string? UnitName { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public string CostTypeName => Codes.CostTypeName(CostType);
}

public sealed class CostActual
{
    public int CostId { get; set; }
    public string CostNo { get; set; } = "";
    public DateTime CostDate { get; set; } = DateTime.Today;
    public string SegmentCode { get; set; } = "01";
    public int? ConstructionId { get; set; }
    public int? DevProjectId { get; set; }
    public int? LotId { get; set; }
    public int? OrderId { get; set; }
    public int? RepairOrderId { get; set; }
    public string CostType { get; set; } = "OUTSOURCE";
    public int? SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal TaxAmount { get; set; }
    public int? PayableId { get; set; }
    public string CostTypeName => Codes.CostTypeName(CostType);
}

public sealed class Handover
{
    public int HandoverId { get; set; }
    public string HandoverNo { get; set; } = "";
    public int ContractId { get; set; }
    public string ContractNo { get; set; } = "";
    public int LotId { get; set; }
    public string LotName { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public DateTime HandoverDate { get; set; } = DateTime.Today;
    public DateTime? InspectionDate { get; set; }
    public int DefectCount { get; set; }
    public int? StaffUserId { get; set; }
    public string StaffUserName { get; set; } = "";
    public int KeyCount { get; set; }
    public string Status { get; set; } = "PLAN";
    public string? Remarks { get; set; }

    public string StatusName => Status == "DONE" ? "実施済" : "予定";
}
