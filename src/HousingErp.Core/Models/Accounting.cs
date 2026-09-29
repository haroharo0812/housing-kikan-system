namespace HousingErp.Core.Models;

/// <summary>請求。5 事業すべての売上請求をここに集約する。</summary>
public sealed class Invoice
{
    public int InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public DateTime InvoiceDate { get; set; } = DateTime.Today;
    public string SegmentCode { get; set; } = "";
    public string SegmentName { get; set; } = "";
    public string SourceType { get; set; } = "OTHER";
    public int? SourceId { get; set; }
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string? BillingYm { get; set; }
    public string Subject { get; set; } = "";
    public decimal SubTotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal ReceivedAmount { get; set; }
    public DateTime? DueDate { get; set; }
    public string Status { get; set; } = "OPEN";
    public int? JournalId { get; set; }
    public string? Remarks { get; set; }
    public List<InvoiceLine> Lines { get; set; } = new();

    public decimal UnpaidAmount => TotalAmount - ReceivedAmount;
    public string StatusName => Codes.InvoiceStatusName(Status);
    public string SourceTypeName => Codes.InvoiceSourceName(SourceType);
    public bool IsOverdue => DueDate.HasValue && DueDate.Value < DateTime.Today && UnpaidAmount > 0;
}

public sealed class InvoiceLine
{
    public int LineId { get; set; }
    public int InvoiceId { get; set; }
    public int LineNumber { get; set; }
    public int? ItemId { get; set; }
    public string ItemName { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string? UnitName { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int? TaxClassId { get; set; }
    public decimal TaxAmount { get; set; }
    public int? AccountId { get; set; }
    public string? Note { get; set; }
}

public sealed class Receipt
{
    public int ReceiptId { get; set; }
    public string ReceiptNo { get; set; } = "";
    public DateTime ReceiptDate { get; set; } = DateTime.Today;
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string? PayerName { get; set; }
    public decimal Amount { get; set; }
    public decimal AppliedAmount { get; set; }
    public string Method { get; set; } = "TRANSFER";
    public string? BankName { get; set; }
    public string? SegmentCode { get; set; }
    public int? JournalId { get; set; }
    public string? Remarks { get; set; }

    public decimal UnappliedAmount => Amount - AppliedAmount;
    public string MethodName => Codes.PaymentMethodName(Method);
}

public sealed class ReceiptDetail
{
    public int DetailId { get; set; }
    public int ReceiptId { get; set; }
    public int InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public decimal AppliedAmount { get; set; }
}

public sealed class Payable
{
    public int PayableId { get; set; }
    public string PayableNo { get; set; } = "";
    public DateTime PayableDate { get; set; } = DateTime.Today;
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string? SegmentCode { get; set; }
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }
    public string Subject { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public DateTime? DueDate { get; set; }
    public string Status { get; set; } = "OPEN";
    public int? JournalId { get; set; }

    public decimal UnpaidAmount => TotalAmount - PaidAmount;
    public string StatusName => Codes.PayableStatusName(Status);
}

public sealed class Payment
{
    public int PaymentId { get; set; }
    public string PaymentNo { get; set; } = "";
    public DateTime PaymentDate { get; set; } = DateTime.Today;
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public decimal Amount { get; set; }
    public string Method { get; set; } = "TRANSFER";
    public int? JournalId { get; set; }
    public string? Remarks { get; set; }
    public string MethodName => Codes.PaymentMethodName(Method);
}

public sealed class Journal
{
    public int JournalId { get; set; }
    public string JournalNo { get; set; } = "";
    public DateTime JournalDate { get; set; } = DateTime.Today;
    public string? SegmentCode { get; set; }
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }
    public string Summary { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = "FIXED";
    public int? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<JournalLine> Lines { get; set; } = new();

    /// <summary>借方合計と貸方合計が一致しているか。</summary>
    public bool IsBalanced =>
        Lines.Where(l => l.DebitCredit == "D").Sum(l => l.Amount)
        == Lines.Where(l => l.DebitCredit == "C").Sum(l => l.Amount);
}

public sealed class JournalLine
{
    public int LineId { get; set; }
    public int JournalId { get; set; }
    public int LineNumber { get; set; }
    public string DebitCredit { get; set; } = "D";
    public int AccountId { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public decimal Amount { get; set; }
    public int? TaxClassId { get; set; }
    public decimal TaxAmount { get; set; }
    public int? PartnerId { get; set; }
    public int? DepartmentId { get; set; }
    public string? Note { get; set; }

    public string DebitCreditName => DebitCredit == "D" ? "借方" : "貸方";
}

/// <summary>滞納一覧 (v_arrears)。</summary>
public sealed class ArrearsRow
{
    public int InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string SegmentCode { get; set; } = "";
    public string SegmentName { get; set; } = "";
    public int PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string? BillingYm { get; set; }
    public string Subject { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal ReceivedAmount { get; set; }
    public decimal UnpaidAmount { get; set; }
    public DateTime? DueDate { get; set; }
    public int OverdueDays { get; set; }
}
