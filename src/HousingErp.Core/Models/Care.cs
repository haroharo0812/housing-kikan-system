namespace HousingErp.Core.Models;

/*====================================================================
 * ④ 高齢者施設管理事業
 *==================================================================*/

public sealed class CareFacility
{
    public int FacilityId { get; set; }
    public string FacilityCode { get; set; } = "";
    public string FacilityName { get; set; } = "";
    public string FacilityType { get; set; } = "SERVICED";
    public string? Address { get; set; }
    public string? Tel { get; set; }
    public DateTime? OpenDate { get; set; }
    public int Capacity { get; set; }
    public int StaffCount { get; set; }
    public string? LicenseNo { get; set; }
    public int? ManagerUserId { get; set; }
    public string ManagerUserName { get; set; } = "";
    public bool IsActive { get; set; } = true;

    /* 一覧用の集計 */
    public int RoomCount { get; set; }
    public int OccupiedCount { get; set; }

    public decimal OccupancyRate =>
        RoomCount <= 0 ? 0 : Math.Round(100m * OccupiedCount / RoomCount, 1);

    /// <summary>
    /// 入居者数に対する職員数の比率 (「3 対 1」の 3 にあたる値)。
    /// 介護付有料老人ホームでは、要介護者 3 人に対し常勤換算で 1 人以上が基準。
    /// ここでは常勤換算ではなく在籍人数での目安を出す。
    /// </summary>
    public decimal StaffRatio =>
        StaffCount <= 0 ? 0 : Math.Round((decimal)OccupiedCount / StaffCount, 2);

    public string FacilityTypeName => Codes.FacilityTypeName(FacilityType);
    public override string ToString() => FacilityName;
}

/// <summary>施設別の入居率 (v_care_occupancy)。</summary>
public sealed class CareOccupancy
{
    public int FacilityId { get; set; }
    public string FacilityCode { get; set; } = "";
    public string FacilityName { get; set; } = "";
    public string FacilityType { get; set; } = "";
    public int Capacity { get; set; }
    public int RoomCount { get; set; }
    public int OccupiedCount { get; set; }
    public decimal OccupancyRate { get; set; }
    public int StaffCount { get; set; }
    public string FacilityTypeName => Codes.FacilityTypeName(FacilityType);
}

public sealed class CareRoom
{
    public int CareRoomId { get; set; }
    public int FacilityId { get; set; }
    public string FacilityName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public string RoomType { get; set; } = "SINGLE";
    public int FloorNo { get; set; }
    public decimal Area { get; set; }
    public decimal Rent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal MealFee { get; set; }
    public string Status { get; set; } = "VACANT";

    public string ResidentName { get; set; } = "";
    public decimal MonthlyTotal => Rent + CommonFee + MealFee;
    public string RoomTypeName => Codes.CareRoomTypeName(RoomType);
    public string StatusName => Codes.RoomStatusName(Status);
    public override string ToString() => $"{FacilityName} {RoomNo}";
}

public sealed class CareService
{
    public int CareServiceId { get; set; }
    public string ServiceCode { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string ServiceType { get; set; } = "INSURED";
    public int UnitPoint { get; set; }
    public decimal UnitPrice { get; set; }
    public string? UnitName { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsInsured => ServiceType == "INSURED";
    public string ServiceTypeName => Codes.CareServiceTypeName(ServiceType);

    /// <summary>
    /// 利用者の自己負担額。
    /// 介護保険のサービスは「単位数 × 単価 10 円 × 自己負担割合」、自費サービスは単価そのもの。
    /// </summary>
    public decimal CalcCopay(decimal copayRate)
        => IsInsured ? Math.Round(UnitPoint * 10m * copayRate, 0) : UnitPrice;

    public override string ToString() => $"{ServiceCode} {ServiceName}";
}

public sealed class Resident
{
    public int ResidentId { get; set; }
    public string ResidentNo { get; set; } = "";
    public string ResidentName { get; set; } = "";
    public string? ResidentKana { get; set; }
    public string? Gender { get; set; }
    public DateTime? BirthDate { get; set; }
    public string CareLevel { get; set; } = "SELF";
    public string? InsuranceNo { get; set; }
    public decimal CopayRate { get; set; } = 0.10m;
    public string? FamilyName { get; set; }
    public string? FamilyTel { get; set; }
    public string? FamilyRelation { get; set; }
    public int? PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string Status { get; set; } = "ACTIVE";
    public string? Remarks { get; set; }

    public string FacilityName { get; set; } = "";
    public string RoomNo { get; set; } = "";

    public int? Age
    {
        get
        {
            if (!BirthDate.HasValue) return null;
            var today = DateTime.Today;
            var age = today.Year - BirthDate.Value.Year;
            if (BirthDate.Value.Date > today.AddYears(-age)) age--;
            return age;
        }
    }

    public string GenderName => Gender == "M" ? "男性" : Gender == "F" ? "女性" : "";
    public string CareLevelName => Codes.CareLevelName(CareLevel);
    public string StatusName => Codes.ResidentStatusName(Status);
    public string CopayRateDisplay => $"{CopayRate * 100:0}割";
    public override string ToString() => $"{ResidentNo} {ResidentName}";
}

public sealed class CareContract
{
    public int CareContractId { get; set; }
    public string ContractNo { get; set; } = "";
    public int ResidentId { get; set; }
    public string ResidentName { get; set; } = "";
    public string CareLevel { get; set; } = "";
    public decimal CopayRate { get; set; }
    public int? BillingPartnerId { get; set; }
    public string BillingPartnerName { get; set; } = "";
    public int CareRoomId { get; set; }
    public string FacilityName { get; set; } = "";
    public string RoomNo { get; set; } = "";
    public DateTime ContractDate { get; set; } = DateTime.Today;
    public DateTime MoveInDate { get; set; } = DateTime.Today;
    public DateTime? MoveOutDate { get; set; }
    public decimal EntranceFee { get; set; }
    public decimal Rent { get; set; }
    public decimal CommonFee { get; set; }
    public decimal MealFee { get; set; }
    public string Status { get; set; } = "DRAFT";
    public int? StaffUserId { get; set; }
    public string? Remarks { get; set; }

    public decimal MonthlyBase => Rent + CommonFee + MealFee;
    public string CareLevelName => Codes.CareLevelName(CareLevel);
    public string StatusName => Codes.LeaseStatusName(Status);
    public override string ToString() => $"{ContractNo} {ResidentName}";
}

public sealed class CareUsage
{
    public int UsageId { get; set; }
    public int CareContractId { get; set; }
    public string ResidentName { get; set; } = "";
    public int CareServiceId { get; set; }
    public string ServiceName { get; set; } = "";
    public string ServiceType { get; set; } = "";
    public DateTime UsageDate { get; set; } = DateTime.Today;
    public decimal Quantity { get; set; } = 1;
    public int Points { get; set; }
    public decimal Amount { get; set; }
    public string BillingYm { get; set; } = "";
    public int? InvoiceId { get; set; }
    public int? StaffUserId { get; set; }
    public string? Note { get; set; }

    public string ServiceTypeName => Codes.CareServiceTypeName(ServiceType);
}

public sealed class StaffShift
{
    public int ShiftId { get; set; }
    public int FacilityId { get; set; }
    public string FacilityName { get; set; } = "";
    public DateTime ShiftDate { get; set; } = DateTime.Today;
    public int UserId { get; set; }
    public string UserName { get; set; } = "";
    public string ShiftType { get; set; } = "DAY";
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? EndTime { get; set; }
    public string? JobType { get; set; }
    public string? Note { get; set; }

    public string ShiftTypeName => Codes.ShiftTypeName(ShiftType);
    public string TimeRange =>
        StartTime.HasValue && EndTime.HasValue
            ? $"{StartTime.Value:hh\\:mm}〜{EndTime.Value:hh\\:mm}"
            : "";
}
