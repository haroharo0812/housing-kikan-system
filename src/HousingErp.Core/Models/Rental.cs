namespace HousingErp.Core.Models;

/*====================================================================
 * ③ 賃貸事業
 *==================================================================*/

public sealed class RentalBuilding
{
    public int BuildingId { get; set; }
    public string BuildingCode { get; set; } = "";
    public string BuildingName { get; set; } = "";
    public string? Address { get; set; }
    public string BuildingType { get; set; } = "APARTMENT";
    public string? StructureName { get; set; }
    public int BuiltYear { get; set; }
    public int RoomCount { get; set; }
    public int? OwnerPartnerId { get; set; }
    public string OwnerName { get; set; } = "";
    public string ManageType { get; set; } = "OWNED";
    public int? ManagerUserId { get; set; }
    public string ManagerUserName { get; set; } = "";
    public bool IsActive { get; set; } = true;

    /* 一覧用の集計 */
    public int OccupiedCount { get; set; }
    public int VacantCount { get; set; }
    public decimal MonthlyRentTotal { get; set; }
    public decimal PotentialRentTotal { get; set; }

    public decimal OccupancyRate =>
        RoomCount <= 0 ? 0 : Math.Round(100m * OccupiedCount / RoomCount, 1);

    /// <summary>満室想定との差額 (空室損)。</summary>
    public decimal VacancyLoss => PotentialRentTotal - MonthlyRentTotal;

    public string BuildingTypeName => Codes.BuildingTypeName(BuildingType);
    public string ManageTypeName => Codes.ManageTypeName(ManageType);
    public override string ToString() => BuildingName;
}

/// <summary>建物別の稼働率 (v_rental_occupancy)。</summary>
public sealed class RentalOccupancy
{
    public int BuildingId { get; set; }
    public string BuildingCode { get; set; } = "";
    public string BuildingName { get; set; } = "";
    public int RoomCount { get; set; }
    public int OccupiedCount { get; set; }
    public int VacantCount { get; set; }
    public decimal OccupancyRate { get; set; }
    public decimal MonthlyRentTotal { get; set; }
    public decimal PotentialRentTotal { get; set; }
    public decimal VacancyLoss => PotentialRentTotal - MonthlyRentTotal;
}

public sealed class RentalRoom
{
    public int RoomId { get; set; }
    public int BuildingId { get; set; }
    public string BuildingName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public string? FloorPlan { get; set; }
    public decimal Area { get; set; }
    public int FloorNo { get; set; }
    public decimal Rent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal ParkingFee { get; set; }
    public decimal DepositMonths { get; set; } = 1;
    public decimal KeyMoneyMonths { get; set; } = 1;
    public string Status { get; set; } = "VACANT";
    public string? Remarks { get; set; }

    public string TenantName { get; set; } = "";
    public decimal MonthlyTotal => Rent + CommonFee + ParkingFee;
    public string StatusName => Codes.RoomStatusName(Status);
    public override string ToString() => $"{BuildingName} {RoomNo}";
}

public sealed class RentalApplication
{
    public int ApplicationId { get; set; }
    public string ApplicationNo { get; set; } = "";
    public int RoomId { get; set; }
    public string BuildingName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public string ApplicantName { get; set; } = "";
    public string? ApplicantKana { get; set; }
    public string? Tel { get; set; }
    public string? Email { get; set; }
    public string? Occupation { get; set; }
    public decimal AnnualIncome { get; set; }
    public string? GuarantorName { get; set; }
    public int? GuaranteeCompanyId { get; set; }
    public string GuaranteeCompanyName { get; set; } = "";
    public DateTime ApplicationDate { get; set; } = DateTime.Today;
    public DateTime? DesiredMoveIn { get; set; }
    public string ScreeningResult { get; set; } = "PENDING";
    public DateTime? ScreeningDate { get; set; }
    public string? ScreeningNote { get; set; }
    public int? StaffUserId { get; set; }
    public string StaffUserName { get; set; } = "";

    public decimal RoomRent { get; set; }

    /// <summary>年収に対する家賃負担率 (%)。入居審査の目安に使う。</summary>
    public decimal RentBurdenRate =>
        AnnualIncome <= 0 ? 0 : Math.Round(RoomRent * 12 / AnnualIncome * 100, 1);

    public string ScreeningResultName => Codes.ScreeningResultName(ScreeningResult);
}

public sealed class LeaseContract
{
    public int LeaseId { get; set; }
    public string ContractNo { get; set; } = "";
    public int RoomId { get; set; }
    public string BuildingName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public int? ApplicationId { get; set; }
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public DateTime ContractDate { get; set; } = DateTime.Today;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today.AddYears(2);
    public int ContractMonths { get; set; } = 24;
    public decimal Rent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal ParkingFee { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal KeyMoney { get; set; }
    public byte PaymentDay { get; set; } = 27;
    public int RenewalCount { get; set; }
    public string Status { get; set; } = "DRAFT";
    public int? StaffUserId { get; set; }
    public string StaffUserName { get; set; } = "";
    public string? Remarks { get; set; }

    public decimal MonthlyTotal => Rent + CommonFee + ParkingFee;
    public string StatusName => Codes.LeaseStatusName(Status);

    /// <summary>契約満了までの日数。更新案内の対象抽出に使う。</summary>
    public int DaysToExpiry => (EndDate - DateTime.Today).Days;
    public bool IsRenewalDue => Status == "ACTIVE" && DaysToExpiry <= 90 && DaysToExpiry >= 0;

    public override string ToString() => $"{ContractNo} {PartnerName}";
}

public sealed class LeaseBilling
{
    public int BillingId { get; set; }
    public int LeaseId { get; set; }
    public string ContractNo { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string BuildingName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public string BillingYm { get; set; } = "";
    public decimal Rent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal ParkingFee { get; set; }
    public decimal OtherAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public int? InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string InvoiceStatus { get; set; } = "";
    public string? Note { get; set; }

    public string BillingYmDisplay =>
        BillingYm.Length == 6 ? $"{BillingYm[..4]}年{BillingYm[4..]}月" : BillingYm;
    public string InvoiceStatusName => Codes.InvoiceStatusName(InvoiceStatus);
}

public sealed class LeaseTermination
{
    public int TerminationId { get; set; }
    public int LeaseId { get; set; }
    public string ContractNo { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string BuildingName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public DateTime NoticeDate { get; set; } = DateTime.Today;
    public DateTime MoveOutDate { get; set; } = DateTime.Today;
    public string? Reason { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal RestorationCost { get; set; }
    public decimal UnpaidAmount { get; set; }
    public decimal RefundAmount { get; set; }
    public DateTime? SettledDate { get; set; }
    public string Status { get; set; } = "NOTICE";
    public int? StaffUserId { get; set; }
    public string? Remarks { get; set; }

    /// <summary>敷金から原状回復費と未収分を差し引いた返還額。マイナスなら追加請求。</summary>
    public decimal CalcRefund() => DepositAmount - RestorationCost - UnpaidAmount;
    public bool IsAdditionalCharge => CalcRefund() < 0;
    public string StatusName => Codes.TerminationStatusName(Status);
}
