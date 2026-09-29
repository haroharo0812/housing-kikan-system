namespace HousingErp.Core.Models;

/// <summary>事業セグメント。本システムが扱う 5 事業。</summary>
public sealed class Segment
{
    public string SegmentCode { get; set; } = "";
    public string SegmentName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public override string ToString() => SegmentName;
}

public sealed class Department
{
    public int DepartmentId { get; set; }
    public string DepartmentCode { get; set; } = "";
    public string DepartmentName { get; set; } = "";
    public string? SegmentCode { get; set; }
    public int? ParentId { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public override string ToString() => DepartmentName;
}

public sealed class User
{
    public int UserId { get; set; }
    public string LoginId { get; set; } = "";
    public string UserName { get; set; } = "";
    public string? UserKana { get; set; }
    public string PasswordHash { get; set; } = "";
    public int? DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "";
    public string RoleCode { get; set; } = "STAFF";
    public string? Email { get; set; }
    public decimal ApprovalLimit { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }

    public string RoleName => Codes.RoleName(RoleCode);
    public bool IsAdmin => RoleCode == "ADMIN";
    public override string ToString() => UserName;
}

public sealed class Feature
{
    public string FeatureCode { get; set; } = "";
    public string FeatureName { get; set; } = "";
    public string? SegmentCode { get; set; }
    public int SortOrder { get; set; }
    public bool CanView { get; set; }
    public bool CanEdit { get; set; }
}

public sealed class Partner
{
    public int PartnerId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string? PartnerKana { get; set; }
    public string PartnerType { get; set; } = "CUSTOMER";
    public bool IsIndividual { get; set; }
    public string? PostalCode { get; set; }
    public string? Address { get; set; }
    public string? Tel { get; set; }
    public string? Email { get; set; }
    public string? ContactName { get; set; }
    public string? InvoiceRegNo { get; set; }
    public byte ClosingDay { get; set; } = 31;
    public byte PaymentMonths { get; set; } = 1;
    public byte PaymentDay { get; set; } = 31;
    public string? BankName { get; set; }
    public string? BranchName { get; set; }
    public string? AccountNumber { get; set; }
    public string? AccountHolder { get; set; }
    public string? Remarks { get; set; }
    public bool IsActive { get; set; } = true;

    public string PartnerTypeName => Codes.PartnerTypeName(PartnerType);
    public override string ToString() => $"{PartnerCode} {PartnerName}";
}

public sealed class Account
{
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string AccountType { get; set; } = "";
    public string DebitCredit { get; set; } = "D";
    public bool IsActive { get; set; } = true;
    public override string ToString() => $"{AccountCode} {AccountName}";
}

public sealed class TaxClass
{
    public int TaxClassId { get; set; }
    public string TaxClassCode { get; set; } = "";
    public string TaxClassName { get; set; } = "";
    public decimal TaxRate { get; set; }
    public bool IsReduced { get; set; }
    public bool IsNonTaxable { get; set; }
    public override string ToString() => TaxClassName;
}

public sealed class Item
{
    public int ItemId { get; set; }
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string ItemCategory { get; set; } = "";
    public string? SegmentCode { get; set; }
    public string? UnitName { get; set; }
    public decimal UnitPrice { get; set; }
    public int? TaxClassId { get; set; }
    public int? AccountId { get; set; }
    public bool IsActive { get; set; } = true;
    public override string ToString() => $"{ItemCode} {ItemName}";
}

/// <summary>承認タスク。TargetType + TargetId で各業務伝票を指す。</summary>
public sealed class ApprovalTask
{
    public int TaskId { get; set; }
    public string TargetType { get; set; } = "";
    public int TargetId { get; set; }
    public string TargetNo { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public string? SegmentCode { get; set; }
    public int StepNo { get; set; }
    public string StepName { get; set; } = "";
    public int? ApproverUserId { get; set; }
    public string? ApproverRole { get; set; }
    public string Status { get; set; } = "PENDING";
    public int RequestedBy { get; set; }
    public string RequestedByName { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public int? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? Comment { get; set; }

    public string StatusName => Codes.ApprovalStatusName(Status);
    public string TargetTypeName => Codes.TargetTypeName(TargetType);
}

public sealed class ApprovalHistory
{
    public int HistoryId { get; set; }
    public string TargetType { get; set; } = "";
    public int TargetId { get; set; }
    public int StepNo { get; set; }
    public string Action { get; set; } = "";
    public int ActedBy { get; set; }
    public string ActedByName { get; set; } = "";
    public DateTime ActedAt { get; set; }
    public string? Comment { get; set; }
    public string ActionName => Codes.ApprovalActionName(Action);
}

public sealed class ApprovalRule
{
    public int RuleId { get; set; }
    public string TargetType { get; set; } = "";
    public string? SegmentCode { get; set; }
    public decimal AmountFrom { get; set; }
    public decimal? AmountTo { get; set; }
    public int StepNo { get; set; }
    public string ApproverRole { get; set; } = "";
    public int? ApproverUserId { get; set; }
    public string StepName { get; set; } = "";
}

public sealed class AuditLog
{
    public long LogId { get; set; }
    public DateTime LoggedAt { get; set; }
    public int? UserId { get; set; }
    public string? LoginId { get; set; }
    public string? FeatureCode { get; set; }
    public string Action { get; set; } = "";
    public string? TargetType { get; set; }
    public int? TargetId { get; set; }
    public string? Detail { get; set; }
}

public sealed class SystemConfig
{
    public int ConfigId { get; set; }
    public string CompanyName { get; set; } = "";
    public string? CompanyKana { get; set; }
    public string? PostalCode { get; set; }
    public string? Address { get; set; }
    public string? Tel { get; set; }
    public string? InvoiceRegNo { get; set; }
    public byte FiscalStartMonth { get; set; } = 4;
}
