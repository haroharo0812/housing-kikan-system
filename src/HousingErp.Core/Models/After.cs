namespace HousingErp.Core.Models;

/*====================================================================
 * ⑤ アフター定期メンテナンス事業
 *==================================================================*/

public sealed class WarrantyType
{
    public int WarrantyTypeId { get; set; }
    public string WarrantyCode { get; set; } = "";
    public string WarrantyName { get; set; } = "";
    public int WarrantyMonths { get; set; }
    public bool IsStatutory { get; set; }
    public string? Remarks { get; set; }

    public string PeriodDisplay =>
        WarrantyMonths % 12 == 0 ? $"{WarrantyMonths / 12}年" : $"{WarrantyMonths}か月";
    public override string ToString() => WarrantyName;
}

public sealed class InspectionPlan
{
    public int PlanId { get; set; }
    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
    public int ElapsedMonths { get; set; }
    public bool IsFree { get; set; } = true;
    public decimal StandardFee { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public override string ToString() => PlanName;
}

public sealed class DeliveredProperty
{
    public int PropertyId { get; set; }
    public string PropertyNo { get; set; } = "";
    public int? LotId { get; set; }
    public int? HandoverId { get; set; }
    public string PropertyName { get; set; } = "";
    public string? Address { get; set; }
    public int OwnerPartnerId { get; set; }
    public string OwnerName { get; set; } = "";
    public string? OwnerTel { get; set; }
    public DateTime DeliveryDate { get; set; } = DateTime.Today;
    public decimal BuildingArea { get; set; }
    public string? FloorPlan { get; set; }
    public int? ChargeUserId { get; set; }
    public string ChargeUserName { get; set; } = "";
    public decimal MaintenanceFee { get; set; }
    public bool IsUnderContract { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public string? Remarks { get; set; }

    /* 一覧用の集計 */
    public int OpenDefectCount { get; set; }
    public DateTime? NextInspectionDate { get; set; }

    /// <summary>引渡しからの経過月数。</summary>
    public int ElapsedMonths
    {
        get
        {
            var today = DateTime.Today;
            var months = (today.Year - DeliveryDate.Year) * 12 + today.Month - DeliveryDate.Month;
            if (today.Day < DeliveryDate.Day) months--;
            return Math.Max(months, 0);
        }
    }

    public string ElapsedDisplay => $"{ElapsedMonths / 12}年{ElapsedMonths % 12}か月";
    public override string ToString() => $"{PropertyNo} {PropertyName}";
}

public sealed class Warranty
{
    public int WarrantyId { get; set; }
    public int PropertyId { get; set; }
    public string PropertyName { get; set; } = "";
    public int WarrantyTypeId { get; set; }
    public string WarrantyName { get; set; } = "";
    public bool IsStatutory { get; set; }
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today;
    public string? CertificateNo { get; set; }
    public string? InsurerName { get; set; }
    public string? Note { get; set; }

    public bool IsValid => EndDate >= DateTime.Today;
    public int RemainingDays => (EndDate - DateTime.Today).Days;
    public string ValidityName => IsValid ? "有効" : "期間満了";
}

public sealed class Inspection
{
    public int InspectionId { get; set; }
    public string InspectionNo { get; set; } = "";
    public int PropertyId { get; set; }
    public string PropertyNo { get; set; } = "";
    public string PropertyName { get; set; } = "";
    public string? Address { get; set; }
    public string OwnerName { get; set; } = "";
    public string? OwnerTel { get; set; }
    public int PlanId { get; set; }
    public string PlanName { get; set; } = "";
    public DateTime ScheduledDate { get; set; } = DateTime.Today;
    public DateTime? ActualDate { get; set; }
    public int? StaffUserId { get; set; }
    public string StaffName { get; set; } = "";
    public string Status { get; set; } = "SCHEDULED";
    public string? ResultSummary { get; set; }
    public int DefectFound { get; set; }
    public decimal FeeAmount { get; set; }
    public int? InvoiceId { get; set; }
    public List<InspectionItem> Items { get; set; } = new();

    /// <summary>予定日からの経過日数。プラスなら予定日を過ぎている。</summary>
    public int ElapsedDays => (DateTime.Today - ScheduledDate).Days;

    /// <summary>未実施のまま予定日を過ぎているか。</summary>
    public bool IsOverdue => Status is "SCHEDULED" or "CONTACTED" && ElapsedDays > 0;

    public string StatusName => Codes.InspectionStatusName(Status);
    public override string ToString() => $"{InspectionNo} {PlanName}";
}

public sealed class InspectionItem
{
    public int ItemId { get; set; }
    public int InspectionId { get; set; }
    public int LineNumber { get; set; }
    public string PartName { get; set; } = "";
    public string CheckResult { get; set; } = "OK";
    public string? Note { get; set; }

    public bool IsNg => CheckResult == "NG";
    public string CheckResultName => Codes.CheckResultName(CheckResult);
}

public sealed class Defect
{
    public int DefectId { get; set; }
    public string DefectNo { get; set; } = "";
    public int PropertyId { get; set; }
    public string PropertyNo { get; set; } = "";
    public string PropertyName { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public int? InspectionId { get; set; }
    public DateTime ReceivedDate { get; set; } = DateTime.Today;
    public int? ReceivedBy { get; set; }
    public string ReceivedByName { get; set; } = "";
    public string ReceiveType { get; set; } = "CALL";
    public string? PartName { get; set; }
    public string Description { get; set; } = "";
    public string Severity { get; set; } = "MIDDLE";
    public bool IsWarranty { get; set; }
    public int? WarrantyTypeId { get; set; }
    public string WarrantyName { get; set; } = "";
    public string Status { get; set; } = "RECEIVED";
    public int? ChargeUserId { get; set; }
    public string ChargeUserName { get; set; } = "";
    public DateTime? DueDate { get; set; }
    public DateTime? ClosedDate { get; set; }
    public string? Remarks { get; set; }

    public bool IsOpen => Status is "RECEIVED" or "SURVEY" or "REPAIRING";
    public bool IsOverdue => IsOpen && DueDate.HasValue && DueDate.Value < DateTime.Today;
    public int? DaysToDue => DueDate.HasValue ? (DueDate.Value - DateTime.Today).Days : null;

    public string StatusName => Codes.DefectStatusName(Status);
    public string SeverityName => Codes.SeverityName(Severity);
    public string ReceiveTypeName => Codes.ReceiveTypeName(ReceiveType);
    public string ChargeName => IsWarranty ? "無償 (保証内)" : "有償";
    public override string ToString() => $"{DefectNo} {PropertyName}";
}

public sealed class RepairOrder
{
    public int RepairOrderId { get; set; }
    public string RepairNo { get; set; } = "";
    public int? DefectId { get; set; }
    public string DefectNo { get; set; } = "";
    public int PropertyId { get; set; }
    public string PropertyName { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public DateTime OrderDate { get; set; } = DateTime.Today;
    public int? SubconId { get; set; }
    public string SubconName { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime? PlannedDate { get; set; }
    public DateTime? CompletedDate { get; set; }
    public bool IsChargeable { get; set; }
    public decimal EstimateAmount { get; set; }
    public decimal CostAmount { get; set; }
    public decimal BillingAmount { get; set; }
    public int? InvoiceId { get; set; }
    public string Status { get; set; } = "DRAFT";
    public int? ChargeUserId { get; set; }
    public string? Remarks { get; set; }

    /// <summary>有償工事の粗利。無償対応は原価がそのまま持ち出しになる。</summary>
    public decimal GrossProfit => BillingAmount - CostAmount;
    public string ChargeName => IsChargeable ? "有償" : "無償 (保証内)";
    public string StatusName => Codes.RepairStatusName(Status);
    public override string ToString() => $"{RepairNo} {PropertyName}";
}
