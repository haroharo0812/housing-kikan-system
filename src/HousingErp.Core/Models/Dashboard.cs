namespace HousingErp.Core.Models;

/// <summary>セグメント別損益 (v_segment_pl)。</summary>
public sealed class SegmentPl
{
    public string SegmentCode { get; set; } = "";
    public string SegmentName { get; set; } = "";
    public decimal SalesAmount { get; set; }
    public decimal CostAmount { get; set; }
    public decimal GrossProfit { get; set; }
    public int InvoiceCount { get; set; }
    public decimal UnpaidAmount { get; set; }

    public decimal ProfitRate =>
        SalesAmount <= 0 ? 0 : Math.Round(GrossProfit / SalesAmount * 100, 1);
}

/// <summary>ダッシュボードに出す 1 行分の指標。</summary>
public sealed class KpiItem
{
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Value { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>注意喚起として色を変えるか (期日超過・予算超過など)。</summary>
    public bool IsAlert { get; set; }

    public KpiItem() { }

    public KpiItem(string category, string title, string value, string note = "", bool isAlert = false)
    {
        Category = category;
        Title = title;
        Value = value;
        Note = note;
        IsAlert = isAlert;
    }
}

/// <summary>ダッシュボードに出す「やること」。クリックで該当画面へ飛ぶ。</summary>
public sealed class TodoItem
{
    public string FeatureCode { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime? DueDate { get; set; }
    public bool IsOverdue { get; set; }
    public int TargetId { get; set; }
}
